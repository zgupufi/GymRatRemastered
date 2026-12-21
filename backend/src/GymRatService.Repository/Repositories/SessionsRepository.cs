using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.Enums;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace GymRatService.Repository.Repositories;

public class SessionsRepository(GymRatDbContext context) : ISessionsRepository
{
    private const double EpleyRepsDivisor = 30d;

    private const double OneRepMaxTolerance = 0.0001d;

    public async Task<(PagedResult<SessionSummaryDto> Page, IReadOnlyList<DateTimeOffset> Starts)> GetHistoryAsync(
        Guid userId, DateTimeOffset? from, DateTimeOffset? to, PaginationFilter pagination, CancellationToken cancellationToken)
    {
        var sessions = FinishedSessions(userId).AsNoTracking();
        if (from.HasValue)
        {
            sessions = sessions.Where(session => session.StartedAt >= from.Value);
        }

        if (to.HasValue)
        {
            sessions = sessions.Where(session => session.StartedAt < to.Value);
        }

        // Calendar markers cover the entire requested window, independently of the list page.
        var starts = from.HasValue && to.HasValue
            ? await sessions.Select(session => session.StartedAt).ToListAsync(cancellationToken)
            : [];
        var count = from.HasValue && to.HasValue ? starts.Count : await sessions.CountAsync(cancellationToken);
        var items = await sessions
            .OrderByDescending(session => session.StartedAt)
            .ThenByDescending(session => session.Id)
            .Skip(pagination.Skip)
            .Take(pagination.PageSize)
            .Select(session => new SessionSummaryDto(session.Id, session.WorkoutName, session.StartedAt, session.DurationSeconds))
            .ToListAsync(cancellationToken);

        return (new PagedResult<SessionSummaryDto>(items, pagination.Page, pagination.PageSize, count), starts);
    }

    public Task<WorkoutSession?> GetFinishedAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        return FinishedSessions(userId).AsNoTracking()
            .Include(session => session.Sets)
            .ThenInclude(set => set.Exercise)
            .SingleOrDefaultAsync(session => session.Id == id, cancellationToken);
    }

    public async Task<SessionCorrectionResult> CorrectFinishedAsync(
        Guid userId,
        Guid id,
        IReadOnlyList<SessionSetCorrection> changes,
        Func<SessionSet, bool> hitLimitEarly,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // Lock the session row before reading its sets so a concurrent correction or deletion cannot interleave.
        var locked = await FinishedSessions(userId)
            .Where(session => session.Id == id)
            .ExecuteUpdateAsync(update => update.SetProperty(session => session.WorkoutName, session => session.WorkoutName), cancellationToken);
        if (locked == 0)
        {
            return SessionCorrectionResult.SessionNotFound;
        }

        var sets = await context.SessionSets.Where(set => set.SessionId == id).ToListAsync(cancellationToken);
        var byKey = sets.ToLookup(set => (set.ExerciseId, set.SetNumber));
        if (changes.Any(change => byKey[(change.ExerciseId, change.SetNumber)].Count() != 1))
        {
            return SessionCorrectionResult.SetNotFound;
        }

        foreach (var change in changes)
        {
            var set = byKey[(change.ExerciseId, change.SetNumber)].Single();
            set.Reps = change.Reps;
            set.WeightKg = change.WeightKg;
            set.RepsInReserve = change.RepsInReserve;
            set.HitLimitEarly = hitLimitEarly(set);
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return SessionCorrectionResult.Applied;
    }

    public async Task<bool> DeleteFinishedAsync(Guid userId, Guid id, Func<CancellationToken, Task> afterDelete, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var deleted = await FinishedSessions(userId)
            .Where(session => session.Id == id)
            .ExecuteDeleteAsync(cancellationToken);

        if (deleted == 0)
        {
            return false;
        }

        await afterDelete(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return true;
    }

    private IQueryable<WorkoutSession> FinishedSessions(Guid userId) =>
        context.WorkoutSessions.Where(session => session.UserId == userId && session.FinishedAt != null);

    public async Task<WorkoutSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return await context.WorkoutSessions
            .AsNoTracking()
            .Include(session => session.Sets)
            .FirstOrDefaultAsync(session => session.Id == id, cancellationToken);
    }

    public async Task<WorkoutSession?> GetActiveAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await context.WorkoutSessions
            .AsNoTracking()
            .Include(session => session.Sets)
            .Where(session => session.UserId == userId && session.WorkoutId != null && session.FinishedAt == null)
            .OrderByDescending(session => session.Id)
            .Take(1)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<WorkoutSession?> GetOpenAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await context.WorkoutSessions
            .AsNoTracking()
            .Include(session => session.Sets)
            .Where(session => session.UserId == userId && session.FinishedAt == null)
            .OrderByDescending(session => session.Id)
            .Take(1)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> TryAddAsync(WorkoutSession session, CancellationToken cancellationToken)
    {
        context.WorkoutSessions.Add(session);

        try
        {
            await context.SaveChangesAsync(cancellationToken);

            return true;
        }
        catch (DbUpdateException)
        {
            context.Entry(session).State = EntityState.Detached;

            return false;
        }
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await context.WorkoutSessions
            .Where(session => session.Id == id)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task SetReadinessAsync(Guid id, int readiness, CancellationToken cancellationToken)
    {
        await context.WorkoutSessions
            .Where(session => session.Id == id && session.FinishedAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(session => session.Readiness, readiness),
                cancellationToken);
    }

    public async Task<IReadOnlyList<SessionJointAche>> GetJointAchesAsync(Guid userId, IReadOnlyCollection<Guid> exerciseIds, CancellationToken cancellationToken)
    {
        return await context.SessionJointAches
            .AsNoTracking()
            .Where(ache => ache.UserId == userId && exerciseIds.Contains(ache.ExerciseId))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SessionJointAche>> GetSessionJointAchesAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        return await context.SessionJointAches
            .AsNoTracking()
            .Where(ache => ache.SessionId == sessionId)
            .ToListAsync(cancellationToken);
    }

    public async Task ReplaceJointAchesAsync(
        Guid userId, Guid sessionId, IReadOnlyCollection<Guid> exerciseIds, DateTimeOffset recordedAt, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        await context.SessionJointAches
            .Where(ache => ache.SessionId == sessionId)
            .ExecuteDeleteAsync(cancellationToken);

        context.SessionJointAches.AddRange(exerciseIds.Select(exerciseId => new SessionJointAche
        {
            UserId = userId,
            SessionId = sessionId,
            ExerciseId = exerciseId,
            RecordedAt = recordedAt,
        }));

        await context.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<WorkoutSession>> GetFinishedStartedBetweenAsync(Guid userId, DateTimeOffset startedAfter, DateTimeOffset startedUntil, CancellationToken cancellationToken)
    {
        return await context.WorkoutSessions
            .AsNoTracking()
            .Include(session => session.Sets)
            .Where(session => session.UserId == userId && session.FinishedAt != null && session.DurationSeconds != null
                && session.StartedAt > startedAfter && session.StartedAt <= startedUntil)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> HasFinishedStartedByAsync(Guid userId, DateTimeOffset startedUntil, CancellationToken cancellationToken)
    {
        return await context.WorkoutSessions
            .AnyAsync(session => session.UserId == userId && session.FinishedAt != null && session.DurationSeconds != null
                && session.StartedAt <= startedUntil, cancellationToken);
    }

    public async Task<WorkoutSession?> GetLatestUnratedAsync(Guid userId, DateTimeOffset finishedSince, IReadOnlyCollection<Guid> excludedIds, CancellationToken cancellationToken)
    {
        return await context.WorkoutSessions
            .AsNoTracking()
            .Include(session => session.Sets)
            .ThenInclude(set => set.Exercise)
            .Where(session => session.UserId == userId && session.FinishedAt >= finishedSince
                && session.DurationSeconds != null && session.SessionRpe == null && !excludedIds.Contains(session.Id))
            .OrderByDescending(session => session.FinishedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task SetRatingAsync(Guid id, int sessionRpe, DateTimeOffset recordedAt, int? durationOverrideSeconds, CancellationToken cancellationToken)
    {
        await context.WorkoutSessions
            .Where(session => session.Id == id && session.FinishedAt != null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(session => session.SessionRpe, sessionRpe)
                    .SetProperty(session => session.SessionRpeRecordedAt, session => session.SessionRpe == sessionRpe ? session.SessionRpeRecordedAt : recordedAt)
                    .SetProperty(session => session.DurationOverrideSeconds, session => durationOverrideSeconds ?? session.DurationOverrideSeconds),
                cancellationToken);
    }

    public async Task ReplaceSetsAsync(Guid sessionId, Guid exerciseId, IReadOnlyList<SessionSet> sets, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        await context.SessionSets
            .Where(set => set.SessionId == sessionId && set.ExerciseId == exerciseId)
            .ExecuteDeleteAsync(cancellationToken);

        context.SessionSets.AddRange(sets);

        await context.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task FinishAsync(Guid id, DateTimeOffset finishedAt, int durationSeconds, CancellationToken cancellationToken)
    {
        await context.WorkoutSessions
            .Where(session => session.Id == id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(session => session.FinishedAt, finishedAt)
                    .SetProperty(session => session.DurationSeconds, durationSeconds),
                cancellationToken);
    }

    public async Task<WorkoutSession?> GetLastFinishedAsync(Guid userId, Guid workoutId, CancellationToken cancellationToken)
    {
        return await context.WorkoutSessions
            .AsNoTracking()
            .Include(session => session.Sets)
            .Where(session => session.UserId == userId && session.WorkoutId == workoutId && session.DurationSeconds != null)
            .OrderByDescending(session => session.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<int> CountFinishedByWorkoutAsync(Guid userId, Guid workoutId, CancellationToken cancellationToken)
    {
        return await context.WorkoutSessions
            .CountAsync(session => session.UserId == userId && session.WorkoutId == workoutId && session.DurationSeconds != null, cancellationToken);
    }

    public async Task<IReadOnlyList<SessionSet>> GetBestSetPerSessionAsync(Guid userId, Guid exerciseId, DateTimeOffset? since, CancellationToken cancellationToken)
    {
        var sets = context.SessionSets
            .AsNoTracking()
            .Where(set => set.ExerciseId == exerciseId && set.Session!.UserId == userId && set.Session.FinishedAt != null);

        if (since is not null)
        {
            sets = sets.Where(set => set.Session!.StartedAt >= since);
        }

        var scored = sets.Select(set => new
        {
            set.Id,
            set.SessionId,
            OneRepMax = set.Reps == 1 ? (double)set.WeightKg : (double)set.WeightKg * (1 + set.Reps / EpleyRepsDivisor),
        });

        var bestIds = scored
            .Where(set => !scored.Any(other =>
                other.SessionId == set.SessionId && other.OneRepMax > set.OneRepMax + OneRepMaxTolerance))
            .Select(set => set.Id);

        return await context.SessionSets
            .AsNoTracking()
            .Include(set => set.Session)
            .Where(set => bestIds.Contains(set.Id))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SessionSet>> GetRecentSetsAsync(Guid userId, IReadOnlyCollection<Guid> exerciseIds, int sessionCount, CancellationToken cancellationToken)
    {
        var recent = await context.SessionSets
            .AsNoTracking()
            .Where(set => exerciseIds.Contains(set.ExerciseId) && set.Session!.UserId == userId
                && set.Session.FinishedAt != null && set.Session.DurationSeconds != null
                && !context.Deloads.Any(deload => deload.UserId == userId && deload.ExerciseId == set.ExerciseId
                    && (deload.Status == DeloadStatus.Accepted || deload.Status == DeloadStatus.Ended)
                    && set.Session.StartedAt >= deload.StartsAt && set.Session.StartedAt < deload.EndsAt))
            .Select(set => new { set.ExerciseId, set.SessionId })
            .Distinct()
            .GroupBy(pair => pair.ExerciseId)
            .Select(group => new
            {
                ExerciseId = group.Key,
                SessionIds = group.OrderByDescending(pair => pair.SessionId)
                    .Take(sessionCount)
                    .Select(pair => pair.SessionId)
                    .ToList(),
            })
            .ToListAsync(cancellationToken);

        var sessionIds = recent.SelectMany(group => group.SessionIds).Distinct().ToList();
        if (sessionIds.Count == 0)
        {
            return [];
        }

        var sets = await context.SessionSets
            .AsNoTracking()
            .Include(set => set.Session)
            .Where(set => exerciseIds.Contains(set.ExerciseId) && sessionIds.Contains(set.SessionId))
            .ToListAsync(cancellationToken);

        var keys = recent.SelectMany(group => group.SessionIds.Select(id => (group.ExerciseId, SessionId: id))).ToHashSet();

        return sets.Where(set => keys.Contains((set.ExerciseId, set.SessionId))).ToList();
    }

    public async Task<DateTimeOffset?> GetFirstStartAsync(Guid userId, Guid exerciseId, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken)
    {
        return await context.WorkoutSessions
            .Where(session => session.UserId == userId && session.StartedAt >= from && session.StartedAt < until
                && session.Sets.Any(set => set.ExerciseId == exerciseId))
            .OrderBy(session => session.StartedAt)
            .Select(session => (DateTimeOffset?)session.StartedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SessionSet>> GetRecentExerciseSetsAsync(Guid userId, Guid exerciseId, int sessionCount, CancellationToken cancellationToken)
    {
        var sessionIds = await context.SessionSets
            .AsNoTracking()
            .Where(set => set.ExerciseId == exerciseId && set.Session!.UserId == userId && set.Session.DurationSeconds != null)
            .Select(set => set.SessionId)
            .Distinct()
            .OrderByDescending(sessionId => sessionId)
            .Take(sessionCount)
            .ToListAsync(cancellationToken);

        return await context.SessionSets
            .AsNoTracking()
            .Include(set => set.Session)
            .Where(set => set.ExerciseId == exerciseId && sessionIds.Contains(set.SessionId))
            .ToListAsync(cancellationToken);
    }
}
