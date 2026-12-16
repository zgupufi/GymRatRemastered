using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.Errors;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Progression;

namespace GymRatService.Service.Services;

public class SessionRatingsService(
    ISessionsRepository sessionsRepository,
    IWorkoutsRepository workoutsRepository,
    TimeProvider timeProvider) : ISessionRatingsService
{
    private const int SecondsPerMinute = 60;

    public async Task<PendingRatingDto> GetPendingRatingAsync(Guid userId, PendingRatingRequest request, CancellationToken cancellationToken)
    {
        var settings = SessionRatingSettings.Default;
        var now = timeProvider.GetUtcNow();

        var session = await sessionsRepository.GetLatestUnratedAsync(userId, now - settings.RatingWindow, request.SkippedSessionIds, cancellationToken);

        if (session is not { FinishedAt: { } finishedAt, DurationSeconds: { } durationSeconds })
        {
            return new PendingRatingDto(null, null, null, null, false, false);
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
            now - finishedAt >= settings.PromptDelay);
    }

    public async Task SaveRatingAsync(Guid userId, Guid sessionId, SaveSessionRatingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request.SessionRpe);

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
}
