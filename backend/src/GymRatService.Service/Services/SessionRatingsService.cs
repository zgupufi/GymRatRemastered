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

        var session = await sessionsRepository.GetLatestUnratedAsync(userId, now - settings.RatingWindow, request.SkippedSessionIds, cancellationToken);

        if (session is not { FinishedAt: { } finishedAt, DurationSeconds: { } durationSeconds })
        {
            return new PendingRatingDto(null, null, null, null, false, false, []);
        }

        var workout = session.WorkoutId is { } workoutId
            ? await workoutsRepository.GetByIdAsync(workoutId, cancellationToken)
            : null;

        return new PendingRatingDto(
            session.Id,
            session.WorkoutName ?? workout?.Name,
            finishedAt,
            durationSeconds,
            SessionDuration.NeedsCheck(durationSeconds, settings),
            now - finishedAt >= settings.PromptDelay,
            await GetExercisesAsync(session, cancellationToken));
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
