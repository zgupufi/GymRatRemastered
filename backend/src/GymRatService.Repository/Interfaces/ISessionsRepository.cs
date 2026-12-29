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

    Task<SessionCloseResult> CloseOpenAsync(
        Guid userId, Guid id, Func<WorkoutSession, IReadOnlyList<Guid>, (DateTimeOffset FinishedAt, int DurationSeconds)> end, CancellationToken cancellationToken);

    Task<WorkoutSession?> GetOpenHeaderAsync(Guid userId, CancellationToken cancellationToken);

    Task<RecoveredSessionResult> AddRecoveredAsync(
        WorkoutSession session, Func<CancellationToken, Task> afterAdd, CancellationToken cancellationToken);

    Task<CorrectedSetsResult> SaveCorrectedSetsAsync(
        Guid userId,
        Guid sessionId,
        Guid exerciseId,
        IReadOnlyList<SessionSetRequest> sets,
        IReadOnlyList<SessionSetRequest> previousSets,
        SessionSet template,
        Func<SessionSet, bool> hitLimitEarly,
        Func<bool, bool, CancellationToken, Task> afterChange,
        CancellationToken cancellationToken);

    Task<bool> SetReadinessAsync(Guid userId, Guid id, int readiness, CancellationToken cancellationToken);

    Task<IReadOnlyList<SessionJointAche>> GetJointAchesAsync(Guid userId, IReadOnlyCollection<Guid> exerciseIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<SessionJointAche>> GetSessionJointAchesAsync(Guid sessionId, CancellationToken cancellationToken);

    Task<bool> ReplaceJointAchesAsync(Guid userId, Guid sessionId, IReadOnlyCollection<Guid> exerciseIds, DateTimeOffset recordedAt, CancellationToken cancellationToken);

    Task<IReadOnlyList<WorkoutSession>> GetFinishedStartedBetweenAsync(Guid userId, DateTimeOffset startedAfter, DateTimeOffset startedUntil, CancellationToken cancellationToken);

    Task<bool> HasFinishedStartedByAsync(Guid userId, DateTimeOffset startedUntil, CancellationToken cancellationToken);

    Task<WorkoutSession?> GetLatestUnratedAsync(Guid userId, DateTimeOffset finishedSince, IReadOnlyCollection<Guid> excludedIds, CancellationToken cancellationToken);

    Task<Guid?> GetLatestFinishedIdSinceAsync(Guid userId, DateTimeOffset finishedSince, CancellationToken cancellationToken);

    Task SetRatingAsync(Guid id, int sessionRpe, DateTimeOffset recordedAt, int? durationOverrideSeconds, CancellationToken cancellationToken);

    Task<SetsSaveResult> SaveSetsAsync(
        Guid userId,
        Guid sessionId,
        Guid exerciseId,
        IReadOnlyList<SessionSet> sets,
        IReadOnlyList<SessionSetRequest>? previousSets,
        Func<CancellationToken, Task> afterSave,
        CancellationToken cancellationToken);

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

public enum SessionCloseResult
{
    Finished,
    Removed,
    NotOpen,
}

public enum SetsSaveResult
{
    Saved,
    SessionNotOpen,
    SetsChanged,
}

public enum RecoveredSessionResult
{
    Added,
    Exists,
}

public enum CorrectedSetsResult
{
    Saved,
    SessionNotFound,
    SetsChanged,
    LastSet,
}
