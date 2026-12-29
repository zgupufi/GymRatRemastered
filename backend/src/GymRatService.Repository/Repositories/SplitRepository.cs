using GymRatService.Repository.Entities;
using GymRatService.Repository.Extensions;
using GymRatService.Repository.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace GymRatService.Repository.Repositories;

public class SplitRepository(GymRatDbContext context) : ISplitRepository
{
    private const int SetDayAttempts = 3;

    public async Task<IReadOnlyList<SplitDay>> GetByUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await context.SplitDays
            .AsNoTracking()
            .Where(splitDay => splitDay.UserId == userId)
            .Include(splitDay => splitDay.Workout)
            .ThenInclude(workout => workout!.Exercises)
            .ThenInclude(entry => entry.Exercise)
            .OrderBy(splitDay => splitDay.Day)
            .ToListAsync(cancellationToken);
    }

    public async Task SetDayAsync(Guid userId, int day, Guid workoutId, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < SetDayAttempts; attempt++)
        {
            if (await UpdateDayAsync(userId, day, workoutId, cancellationToken))
            {
                return;
            }

            var added = new SplitDay { UserId = userId, Day = day, WorkoutId = workoutId };
            context.SplitDays.Add(added);

            try
            {
                await context.SaveChangesAsync(cancellationToken);

                return;
            }
            catch (DbUpdateException exception) when (exception.IsUniqueViolation())
            {
                context.Entry(added).State = EntityState.Detached;
            }
        }

        throw new InvalidOperationException("Could not assign the split day because it kept changing.");
    }

    private async Task<bool> UpdateDayAsync(Guid userId, int day, Guid workoutId, CancellationToken cancellationToken) =>
        await context.SplitDays
            .Where(splitDay => splitDay.UserId == userId && splitDay.Day == day)
            .ExecuteUpdateAsync(setters => setters.SetProperty(splitDay => splitDay.WorkoutId, workoutId), cancellationToken) > 0;

    public async Task ClearDayAsync(Guid userId, int day, CancellationToken cancellationToken)
    {
        await context.SplitDays
            .Where(splitDay => splitDay.UserId == userId && splitDay.Day == day)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
