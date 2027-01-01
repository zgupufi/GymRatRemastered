using System.Globalization;
using GymRatService.Common.Enums;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Extensions;
using GymRatService.Repository.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace GymRatService.Repository.Repositories;

public class DeloadsRepository(GymRatDbContext context) : IDeloadsRepository
{
    public async Task<IReadOnlyList<Deload>> GetByExercisesAsync(Guid userId, IReadOnlyCollection<Guid> exerciseIds, CancellationToken cancellationToken)
    {
        return await context.Deloads
            .AsNoTracking()
            .Where(deload => deload.UserId == userId && exerciseIds.Contains(deload.ExerciseId))
            .ToListAsync(cancellationToken);
    }

    public async Task<Deload?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return await context.Deloads
            .AsNoTracking()
            .FirstOrDefaultAsync(deload => deload.Id == id, cancellationToken);
    }

    public async Task<PagedResult<Deload>> GetCurrentAsync(Guid userId, DeloadFilter filter, DateTimeOffset reference, DateTimeOffset pendingSince, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var query = context.Deloads
            .AsNoTracking()
            .Where(deload => deload.UserId == userId && deload.Status == DeloadStatus.Accepted
                && ((deload.StartsAt == null && deload.AvailableFrom > pendingSince) || deload.EndsAt > reference));

        query = query.Where(deload => deload.StartsAt != null
            || context.Workouts.Any(workout => workout.UserId == userId && workout.Exercises.Any(entry => entry.ExerciseId == deload.ExerciseId)));

        if (!string.IsNullOrWhiteSpace(filter.Search.Term))
        {
            var term = filter.Search.Term.Trim().ToLower();

            query = query.Where(deload =>
                deload.Exercise!.Name.ToLower().Contains(term)
                || deload.Exercise.Translations.Any(translation => translation.Culture == culture && translation.Name.ToLower().Contains(term)));
        }

        return await query
            .Include(deload => deload.Exercise)
            .ThenInclude(exercise => exercise!.Translations)
            .OrderByDirection(deload => deload.Id, filter.Sort.Direction)
            .ToPagedResultAsync(filter.Pagination, cancellationToken);
    }

    public async Task<bool> TryAddAsync(Deload deload, CancellationToken cancellationToken)
    {
        context.Deloads.Add(deload);

        try
        {
            await context.SaveChangesAsync(cancellationToken);

            return true;
        }
        catch (DbUpdateException exception) when (exception.IsUniqueViolation())
        {
            context.Entry(deload).State = EntityState.Detached;

            return false;
        }
    }

    public async Task StartPendingAsync(Guid userId, Guid exerciseId, DateTimeOffset startsAt, DateTimeOffset endsAt, DateTimeOffset pendingSince, CancellationToken cancellationToken)
    {
        await context.Deloads
            .Where(deload => deload.UserId == userId && deload.ExerciseId == exerciseId
                && deload.Status == DeloadStatus.Accepted && deload.StartsAt == null
                && deload.AvailableFrom <= startsAt && deload.AvailableFrom > pendingSince)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(deload => deload.StartsAt, startsAt)
                    .SetProperty(deload => deload.EndsAt, endsAt),
                cancellationToken);
    }

    public async Task ClearStartAsync(Guid userId, Guid exerciseId, DateTimeOffset startsAt, CancellationToken cancellationToken)
    {
        var started = context.Deloads
            .Where(deload => deload.UserId == userId && deload.ExerciseId == exerciseId && deload.StartsAt == startsAt);

        await started
            .Where(deload => deload.Status == DeloadStatus.Accepted)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(deload => deload.StartsAt, (DateTimeOffset?)null)
                    .SetProperty(deload => deload.EndsAt, (DateTimeOffset?)null),
                cancellationToken);

        await started
            .Where(deload => deload.Status == DeloadStatus.Ended)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(deload => deload.Status, DeloadStatus.Cancelled)
                    .SetProperty(deload => deload.StartsAt, (DateTimeOffset?)null)
                    .SetProperty(deload => deload.EndsAt, (DateTimeOffset?)null),
                cancellationToken);
    }

    public async Task MoveStartAsync(Guid id, DateTimeOffset startsAt, DateTimeOffset endsAt, CancellationToken cancellationToken)
    {
        await context.Deloads
            .Where(deload => deload.Id == id && deload.StartsAt != null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(deload => deload.StartsAt, startsAt)
                    .SetProperty(deload => deload.EndsAt, endsAt),
                cancellationToken);
    }

    public async Task ExpireStartedAsync(Guid id, DateTimeOffset resolvedAt, CancellationToken cancellationToken)
    {
        await context.Deloads
            .Where(deload => deload.Id == id && deload.Status == DeloadStatus.Accepted)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(deload => deload.Status, DeloadStatus.Expired)
                    .SetProperty(deload => deload.StartsAt, (DateTimeOffset?)null)
                    .SetProperty(deload => deload.EndsAt, (DateTimeOffset?)null)
                    .SetProperty(deload => deload.ResolvedAt, resolvedAt),
                cancellationToken);
    }

    public async Task ExpirePendingAsync(Guid userId, Guid exerciseId, DateTimeOffset resolvedAt, CancellationToken cancellationToken)
    {
        await context.Deloads
            .Where(deload => deload.UserId == userId && deload.ExerciseId == exerciseId
                && deload.Status == DeloadStatus.Accepted && deload.StartsAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(deload => deload.Status, DeloadStatus.Expired)
                    .SetProperty(deload => deload.ResolvedAt, resolvedAt),
                cancellationToken);
    }

    public async Task<bool> CancelPendingAsync(Guid id, DateTimeOffset resolvedAt, CancellationToken cancellationToken)
    {
        return await context.Deloads
            .Where(deload => deload.Id == id && deload.Status == DeloadStatus.Accepted && deload.StartsAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(deload => deload.Status, DeloadStatus.Cancelled)
                    .SetProperty(deload => deload.ResolvedAt, resolvedAt),
                cancellationToken) > 0;
    }

    public async Task<bool> EndRunningAsync(Guid id, DateTimeOffset endsAt, DateTimeOffset resolvedAt, CancellationToken cancellationToken)
    {
        return await context.Deloads
            .Where(deload => deload.Id == id && deload.Status == DeloadStatus.Accepted && deload.StartsAt != null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(deload => deload.Status, DeloadStatus.Ended)
                    .SetProperty(deload => deload.EndsAt, endsAt)
                    .SetProperty(deload => deload.ResolvedAt, resolvedAt),
                cancellationToken) > 0;
    }
}
