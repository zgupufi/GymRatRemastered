using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Progression;

namespace GymRatService.Service.Services;

public class SessionRatingsService(
    ISessionsRepository sessionsRepository,
    IWorkoutsRepository workoutsRepository,
    IAbandonedSessionsService abandonedSessions,
    TimeProvider timeProvider) : ISessionRatingsService
{
    private const int SecondsPerMinute = 60;

    public async Task<PendingRatingDto> GetPendingRatingAsync(Guid userId, PendingRatingRequest request, CancellationToken cancellationToken)
    {
        await abandonedSessions.CloseAsync(userId, cancellationToken);

        var settings = SessionRatingSettings.Default;
        var now = timeProvider.GetUtcNow();
        var since = now - settings.RatingWindow;

        var session = await sessionsRepository.GetLatestUnratedAsync(userId, since, request.SkippedSessionIds, cancellationToken);
        var latestId = await sessionsRepository.GetLatestFinishedIdSinceAsync(userId, since, cancellationToken);

        if (session is not { FinishedAt: { } finishedAt, DurationSeconds: { } durationSeconds })
        {
            return new PendingRatingDto(null, null, null, null, false, false, [], await LoadRecentAsync(userId, latestId, null, null, settings, cancellationToken));
        }

        var exercises = await GetExercisesAsync(session, cancellationToken);

        return new PendingRatingDto(
            session.Id,
            await NameOfAsync(session, cancellationToken),
            finishedAt,
            durationSeconds,
            SessionDuration.NeedsCheck(durationSeconds, settings),
            now - finishedAt >= settings.PromptDelay,
            exercises,
            await LoadRecentAsync(userId, latestId, session, exercises, settings, cancellationToken));
    }

    private async Task<RecentSessionDto?> LoadRecentAsync(
        Guid userId,
        Guid? latestId,
        WorkoutSession? pending,
        IReadOnlyList<PendingRatingExerciseDto>? pendingExercises,
        SessionRatingSettings settings,
        CancellationToken cancellationToken)
    {
        if (latestId is not { } id)
        {
            return null;
        }

        var reuse = pending is not null && pendingExercises is not null && pending.Id == id;
        var latest = reuse ? pending : await sessionsRepository.GetFinishedAsync(userId, id, cancellationToken);
        if (latest is not { FinishedAt: { } finishedAt, DurationSeconds: { } durationSeconds })
        {
            return null;
        }

        return new RecentSessionDto(
            latest.Id,
            await NameOfAsync(latest, cancellationToken),
            finishedAt,
            durationSeconds,
            SessionDuration.NeedsCheck(durationSeconds, settings),
            latest.SessionRpe,
            latest.DurationOverrideSeconds is { } overrideSeconds ? (int)Math.Round(overrideSeconds / (double)SecondsPerMinute, MidpointRounding.AwayFromZero) : null,
            reuse && pendingExercises is not null ? pendingExercises : await GetExercisesAsync(latest, cancellationToken));
    }

    private async Task<string?> NameOfAsync(WorkoutSession session, CancellationToken cancellationToken)
    {
        if (session.WorkoutName is not null || session.WorkoutId is not { } workoutId)
        {
            return session.WorkoutName;
        }

        return (await workoutsRepository.GetByIdAsync(workoutId, cancellationToken))?.Name;
    }

    public async Task SaveRatingAsync(Guid userId, Guid sessionId, SaveSessionRatingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request.SessionRpe);

        await abandonedSessions.CloseAsync(userId, cancellationToken);

        var session = await sessionsRepository.GetByIdAsync(sessionId, cancellationToken);

        if (session is null || session.UserId != userId)
        {
            throw new BusinessLogicException(ErrorCodes.SessionNotFound, sessionId);
        }

        if (session.FinishedAt is not { } finishedAt)
        {
            throw new BusinessLogicException(ErrorCodes.SessionNotFinished, sessionId);
        }

        var now = timeProvider.GetUtcNow();

        if (now - finishedAt > SessionRatingSettings.Default.RatingWindow)
        {
            throw new BusinessLogicException(ErrorCodes.SessionRatingWindowClosed, sessionId);
        }

        await sessionsRepository.SetRatingAsync(
            session.Id,
            request.SessionRpe.Value,
            now,
            request.DurationMinutes * SecondsPerMinute,
            cancellationToken);
    }

    public async Task SaveJointAchesAsync(Guid userId, Guid sessionId, SaveJointAchesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request.ExerciseIds);

        await abandonedSessions.CloseAsync(userId, cancellationToken);

        var session = await sessionsRepository.GetByIdAsync(sessionId, cancellationToken);

        if (session is null || session.UserId != userId)
        {
            throw new BusinessLogicException(ErrorCodes.SessionNotFound, sessionId);
        }

        if (session.FinishedAt is not { } finishedAt)
        {
            throw new BusinessLogicException(ErrorCodes.SessionNotFinished, sessionId);
        }

        var now = timeProvider.GetUtcNow();

        if (now - finishedAt > SessionRatingSettings.Default.RatingWindow)
        {
            throw new BusinessLogicException(ErrorCodes.SessionRatingWindowClosed, sessionId);
        }

        var performed = session.Sets.Select(set => set.ExerciseId).ToHashSet();
        var flagged = request.ExerciseIds.Distinct().ToList();

        foreach (var exerciseId in flagged.Where(exerciseId => !performed.Contains(exerciseId)))
        {
            throw new BusinessLogicException(ErrorCodes.SessionExerciseNotFound, exerciseId);
        }

        if (!await sessionsRepository.ReplaceJointAchesAsync(userId, session.Id, flagged, now, cancellationToken))
        {
            throw new BusinessLogicException(ErrorCodes.SessionNotFound, sessionId);
        }
    }

    private async Task<IReadOnlyList<PendingRatingExerciseDto>> GetExercisesAsync(WorkoutSession session, CancellationToken cancellationToken)
    {
        var flagged = (await sessionsRepository.GetSessionJointAchesAsync(session.Id, cancellationToken))
            .Select(ache => ache.ExerciseId)
            .ToHashSet();

        return session.Sets
            .OrderBy(set => set.Id)
            .GroupBy(set => set.ExerciseId)
            .Select(group => new PendingRatingExerciseDto(group.Key, group.First().Exercise.Name, flagged.Contains(group.Key)))
            .ToList();
    }
}
