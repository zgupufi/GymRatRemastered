using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;

namespace GymRatService.Repository.Interfaces;

public interface ISessionsRepository
{
    Task<(PagedResult<SessionHistoryRow> Page, IReadOnlyList<DateTimeOffset> Starts)> GetHistoryAsync(
        Guid userId, DateTimeOffset? from, DateTimeOffset? to, PaginationFilter pagination, CancellationToken cancellationToken);

    Task<WorkoutSession?> GetFinishedAsync(Guid userId, Guid id, CancellationToken cancellationToken);

    Task<SessionCorrectionResult> CorrectFinishedAsync(
        Guid userId,
        Guid id,
        IReadOnlyList<SessionSetCorrection> changes,
        Func<SessionSet, bool> hitLimitEarly,
        CancellationToken cancellationToken);

    Task<bool> DeleteFinishedAsync(Guid userId, Guid id, Func<CancellationToken, Task> afterDelete, CancellationToken cancellationToken);

    Task<WorkoutSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<WorkoutSession?> GetActiveAsync(Guid userId, CancellationToken cancellationToken);

    Task<WorkoutSession?> GetOpenAsync(Guid userId, CancellationToken cancellationToken);

    Task<bool> TryAddAsync(WorkoutSession session, CancellationToken cancellationToken);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken);

    Task SetReadinessAsync(Guid id, int readiness, CancellationToken cancellationToken);

    Task<IReadOnlyList<SessionJointAche>> GetJointAchesAsync(Guid userId, IReadOnlyCollection<Guid> exerciseIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<SessionJointAche>> GetSessionJointAchesAsync(Guid sessionId, CancellationToken cancellationToken);

    Task ReplaceJointAchesAsync(Guid userId, Guid sessionId, IReadOnlyCollection<Guid> exerciseIds, DateTimeOffset recordedAt, CancellationToken cancellationToken);

    Task<IReadOnlyList<WorkoutSession>> GetFinishedStartedBetweenAsync(Guid userId, DateTimeOffset startedAfter, DateTimeOffset startedUntil, CancellationToken cancellationToken);

    Task<bool> HasFinishedStartedByAsync(Guid userId, DateTimeOffset startedUntil, CancellationToken cancellationToken);

    Task<WorkoutSession?> GetLatestUnratedAsync(Guid userId, DateTimeOffset finishedSince, IReadOnlyCollection<Guid> excludedIds, CancellationToken cancellationToken);

    Task<WorkoutSession?> GetLatestFinishedSinceAsync(Guid userId, DateTimeOffset finishedSince, CancellationToken cancellationToken);

    Task SetRatingAsync(Guid id, int sessionRpe, DateTimeOffset recordedAt, int? durationOverrideSeconds, CancellationToken cancellationToken);

    Task ReplaceSetsAsync(Guid sessionId, Guid exerciseId, IReadOnlyList<SessionSet> sets, CancellationToken cancellationToken);

    Task FinishAsync(Guid id, DateTimeOffset finishedAt, int durationSeconds, CancellationToken cancellationToken);

    Task<WorkoutSession?> GetLastFinishedAsync(Guid userId, Guid workoutId, CancellationToken cancellationToken);

    Task<int> CountFinishedByWorkoutAsync(Guid userId, Guid workoutId, CancellationToken cancellationToken);

    Task<IReadOnlyList<SessionSet>> GetFinishedSetsAsync(Guid userId, Guid exerciseId, DateTimeOffset? since, CancellationToken cancellationToken);

    Task<IReadOnlyList<SessionSet>> GetRecentExerciseSetsAsync(Guid userId, Guid exerciseId, int sessionCount, CancellationToken cancellationToken);

    Task<IReadOnlyList<SessionSet>> GetRecentSetsAsync(Guid userId, IReadOnlyCollection<Guid> exerciseIds, int sessionCount, CancellationToken cancellationToken);

    Task<DateTimeOffset?> GetFirstStartAsync(Guid userId, Guid exerciseId, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken);
}

public enum SessionCorrectionResult
{
    Applied,
    SessionNotFound,
    SetNotFound,
}

public sealed record SessionHistoryRow(Guid Id, string? WorkoutName, DateTimeOffset StartedAt, int? DurationSeconds, int? DurationOverrideSeconds);
