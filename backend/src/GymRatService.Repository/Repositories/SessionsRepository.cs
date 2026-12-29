using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.Enums;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Extensions;
using GymRatService.Repository.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace GymRatService.Repository.Repositories;

public class SessionsRepository(GymRatDbContext context) : ISessionsRepository
{
    public async Task<(PagedResult<SessionHistoryRow> Page, IReadOnlyList<DateTimeOffset> Starts)> GetHistoryAsync(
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
            .Select(session => new SessionHistoryRow(
                session.Id,
                context.Workouts.Where(workout => workout.Id == session.WorkoutId).Select(workout => workout.Name).FirstOrDefault() ?? session.WorkoutName,
                session.StartedAt, session.DurationSeconds, session.DurationOverrideSeconds))
            .ToListAsync(cancellationToken);

        return (new PagedResult<SessionHistoryRow>(items, pagination.Page, pagination.PageSize, count), starts);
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

        if (!await LockFinishedAsync(userId, id, cancellationToken))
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

    private async Task<bool> LockOpenAsync(Guid userId, Guid id, CancellationToken cancellationToken) =>
        await context.WorkoutSessions
            .Where(session => session.Id == id && session.UserId == userId && session.FinishedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(session => session.WorkoutName, session => session.WorkoutName), cancellationToken) == 1;

    private async Task<bool> LockFinishedAsync(Guid userId, Guid id, CancellationToken cancellationToken) =>
        await FinishedSessions(userId)
            .Where(session => session.Id == id)
            .ExecuteUpdateAsync(update => update.SetProperty(session => session.WorkoutName, session => session.WorkoutName), cancellationToken) == 1;

    private async Task<IDbContextTransaction?> BeginTransactionIfNoneAsync(CancellationToken cancellationToken) =>
        context.Database.CurrentTransaction is null ? await context.Database.BeginTransactionAsync(cancellationToken) : null;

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
        catch (DbUpdateException exception) when (exception.IsUniqueViolation() || exception.IsForeignKeyViolation())
        {
            context.Entry(session).State = EntityState.Detached;

            return false;
        }
    }

    public async Task<RecoveredSessionResult> AddRecoveredAsync(
        WorkoutSession session, Func<CancellationToken, Task> afterAdd, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginTransactionIfNoneAsync(cancellationToken);

        context.WorkoutSessions.Add(session);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsUniqueViolation())
        {
            context.ChangeTracker.Clear();

            return RecoveredSessionResult.Exists;
        }

        await afterAdd(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return RecoveredSessionResult.Added;
    }

    public async Task<SessionCloseResult> CloseOpenAsync(
        Guid userId, Guid id, Func<WorkoutSession, IReadOnlyList<Guid>, (DateTimeOffset FinishedAt, int DurationSeconds)> end, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginTransactionIfNoneAsync(cancellationToken);

        if (!await LockOpenAsync(userId, id, cancellationToken))
        {
            return SessionCloseResult.NotOpen;
        }

        var session = await context.WorkoutSessions.AsNoTracking().SingleAsync(item => item.Id == id, cancellationToken);
        var setIds = await context.SessionSets.Where(set => set.SessionId == id).Select(set => set.Id).ToListAsync(cancellationToken);

        SessionCloseResult result;
        if (setIds.Count > 0)
        {
            var (finishedAt, durationSeconds) = end(session, setIds);
            await context.WorkoutSessions
                .Where(item => item.Id == id)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(item => item.FinishedAt, finishedAt)
                        .SetProperty(item => item.DurationSeconds, durationSeconds),
                    cancellationToken);
            result = SessionCloseResult.Finished;
        }
        else
        {
            await context.WorkoutSessions.Where(item => item.Id == id).ExecuteDeleteAsync(cancellationToken);
            result = SessionCloseResult.Removed;
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }

    public async Task<WorkoutSession?> GetOpenHeaderAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await context.WorkoutSessions
            .AsNoTracking()
            .Where(session => session.UserId == userId && session.FinishedAt == null)
            .OrderByDescending(session => session.Id)
            .Take(1)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> SetReadinessAsync(Guid userId, Guid id, int readiness, CancellationToken cancellationToken)
    {
        return await context.WorkoutSessions
            .Where(session => session.Id == id && session.UserId == userId && session.FinishedAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(session => session.Readiness, readiness),
                cancellationToken) == 1;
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

    public async Task<bool> ReplaceJointAchesAsync(
        Guid userId, Guid sessionId, IReadOnlyCollection<Guid> exerciseIds, DateTimeOffset recordedAt, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginTransactionIfNoneAsync(cancellationToken);

        if (!await LockFinishedAsync(userId, sessionId, cancellationToken))
        {
            return false;
        }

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

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return true;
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

    public async Task<Guid?> GetLatestFinishedIdSinceAsync(Guid userId, DateTimeOffset finishedSince, CancellationToken cancellationToken)
    {
        return await context.WorkoutSessions
            .Where(session => session.UserId == userId && session.FinishedAt >= finishedSince && session.DurationSeconds != null)
            .OrderByDescending(session => session.FinishedAt)
            .Select(session => (Guid?)session.Id)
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

    public async Task<SetsSaveResult> SaveSetsAsync(
        Guid userId,
        Guid sessionId,
        Guid exerciseId,
        IReadOnlyList<SessionSet> sets,
        IReadOnlyList<SessionSetRequest>? previousSets,
        Func<CancellationToken, Task> afterSave,
        CancellationToken cancellationToken)
    {
        await using var transaction = await BeginTransactionIfNoneAsync(cancellationToken);

        if (!await LockOpenAsync(userId, sessionId, cancellationToken))
        {
            return SetsSaveResult.SessionNotOpen;
        }

        var stored = await context.SessionSets
            .Where(set => set.SessionId == sessionId && set.ExerciseId == exerciseId)
            .ToListAsync(cancellationToken);

        var current = CollapseDuplicates(stored);

        if (previousSets is not null
            && !SameValues(current, previousSets)
            && !SameValues(current, sets.Select(set => new SessionSetRequest(set.Reps, set.WeightKg, set.RepsInReserve)).ToList()))
        {
            return SetsSaveResult.SetsChanged;
        }

        var byNumber = current.ToDictionary(set => set.SetNumber);
        foreach (var set in sets)
        {
            if (byNumber.Remove(set.SetNumber, out var row))
            {
                row.Reps = set.Reps;
                row.WeightKg = set.WeightKg;
                row.RepsInReserve = set.RepsInReserve;
                row.TargetWeightKg = set.TargetWeightKg;
                row.TargetReps = set.TargetReps;
                row.TargetReason = set.TargetReason;
                row.PlannedSets = set.PlannedSets;
                row.PlannedRepsMin = set.PlannedRepsMin;
                row.PlannedRirMin = set.PlannedRirMin;
                row.HitLimitEarly = set.HitLimitEarly;
            }
            else
            {
                context.SessionSets.Add(set);
            }
        }

        context.SessionSets.RemoveRange(byNumber.Values);

        await context.SaveChangesAsync(cancellationToken);
        await afterSave(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return SetsSaveResult.Saved;
    }

    private List<SessionSet> CollapseDuplicates(IEnumerable<SessionSet> stored)
    {
        var current = new List<SessionSet>();
        foreach (var group in stored.GroupBy(set => set.SetNumber))
        {
            var keep = group.OrderByDescending(set => set.Id).First();
            current.Add(keep);
            context.SessionSets.RemoveRange(group.Where(set => set != keep));
        }

        return [.. current.OrderBy(set => set.SetNumber)];
    }

    public async Task<CorrectedSetsResult> SaveCorrectedSetsAsync(
        Guid userId,
        Guid sessionId,
        Guid exerciseId,
        IReadOnlyList<SessionSetRequest> sets,
        IReadOnlyList<SessionSetRequest> previousSets,
        SessionSet template,
        Func<SessionSet, bool> hitLimitEarly,
        Func<bool, bool, CancellationToken, Task> afterChange,
        CancellationToken cancellationToken)
    {
        await using var transaction = await BeginTransactionIfNoneAsync(cancellationToken);

        if (!await LockFinishedAsync(userId, sessionId, cancellationToken))
        {
            return CorrectedSetsResult.SessionNotFound;
        }

        var stored = await context.SessionSets
            .Where(set => set.SessionId == sessionId && set.ExerciseId == exerciseId)
            .ToListAsync(cancellationToken);
        var current = CollapseDuplicates(stored);

        if (!SameValues(current, previousSets) && !SameValues(current, sets))
        {
            return CorrectedSetsResult.SetsChanged;
        }

        if (sets.Count == 0
            && current.Count > 0
            && !await context.SessionSets.AnyAsync(set => set.SessionId == sessionId && set.ExerciseId != exerciseId, cancellationToken))
        {
            return CorrectedSetsResult.LastSet;
        }

        var source = current.Count > 0 ? current[0] : template;
        var byNumber = current.ToDictionary(set => set.SetNumber);
        for (var index = 0; index < sets.Count; index++)
        {
            var number = index + 1;
            var values = sets[index];
            if (!byNumber.Remove(number, out var row))
            {
                row = new SessionSet
                {
                    SessionId = sessionId,
                    ExerciseId = exerciseId,
                    SetNumber = number,
                    TargetWeightKg = source.TargetWeightKg,
                    TargetReps = source.TargetReps,
                    TargetReason = source.TargetReason,
                    PlannedSets = source.PlannedSets,
                    PlannedRepsMin = source.PlannedRepsMin,
                    PlannedRirMin = source.PlannedRirMin,
                };
                context.SessionSets.Add(row);
            }

            row.Reps = values.Reps;
            row.WeightKg = values.WeightKg;
            row.RepsInReserve = values.RepsInReserve;
            row.HitLimitEarly = hitLimitEarly(row);
        }

        context.SessionSets.RemoveRange(byNumber.Values);

        if (sets.Count == 0)
        {
            await context.SessionJointAches
                .Where(ache => ache.SessionId == sessionId && ache.ExerciseId == exerciseId)
                .ExecuteDeleteAsync(cancellationToken);
        }

        await context.SaveChangesAsync(cancellationToken);
        await afterChange(current.Count == 0, sets.Count == 0, cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return CorrectedSetsResult.Saved;
    }

    private static bool SameValues(IReadOnlyList<SessionSet> stored, IReadOnlyList<SessionSetRequest> expected) =>
        stored.Count == expected.Count
        && stored.Select((set, index) => (set, index, expected: expected[index]))
            .All(pair => pair.set.SetNumber == pair.index + 1
                && pair.set.Reps == pair.expected.Reps
                && Math.Round(pair.set.WeightKg, 2) == Math.Round(pair.expected.WeightKg, 2)
                && pair.set.RepsInReserve == pair.expected.RepsInReserve);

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

    public async Task<IReadOnlyList<SessionSet>> GetFinishedSetsAsync(Guid userId, Guid exerciseId, DateTimeOffset? since, CancellationToken cancellationToken)
    {
        var sets = context.SessionSets
            .AsNoTracking()
            .Include(set => set.Session)
            .Where(set => set.ExerciseId == exerciseId && set.Session!.UserId == userId && set.Session.FinishedAt != null);

        if (since is not null)
        {
            sets = sets.Where(set => set.Session!.StartedAt >= since);
        }

        return await sets.ToListAsync(cancellationToken);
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
