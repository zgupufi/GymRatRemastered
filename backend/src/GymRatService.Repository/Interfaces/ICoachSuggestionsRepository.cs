using GymRatService.Common.Enums;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;

namespace GymRatService.Repository.Interfaces;

public interface ICoachSuggestionsRepository
{
    Task AddAsync(CoachSuggestion suggestion, CancellationToken cancellationToken);

    Task<CoachSuggestion?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResult<CoachSuggestion>> GetPendingAsync(Guid userId, CoachSuggestionFilter filter, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetExerciseIdsAwaitingTrainingAsync(Guid userId, Guid workoutId, int minimumSessions, CancellationToken cancellationToken);

    Task<IReadOnlyList<CoachSuggestion>> GetDismissedAwaitingTrainingAsync(Guid userId, Guid workoutId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CoachSuggestion>> GetCreatedSinceAsync(Guid userId, Guid workoutId, DateTimeOffset since, CancellationToken cancellationToken);

    Task<IReadOnlyList<CoachSuggestion>> GetPendingByUserAsync(Guid userId, CancellationToken cancellationToken);

    Task<int> SetStatusAsync(IReadOnlyCollection<Guid> ids, SuggestionStatus status, DateTimeOffset resolvedAt, CancellationToken cancellationToken);

    Task ExpirePendingAsync(Guid userId, Guid workoutId, SuggestionKind kind, Guid? exerciseId, DateTimeOffset resolvedAt, CancellationToken cancellationToken);

    Task<SuggestionApplyOutcome> ApplyAsync(CoachSuggestion suggestion, WorkoutExercise settings, DateTimeOffset resolvedAt, CancellationToken cancellationToken);

    Task<SuggestionApplyOutcome> ClaimAndRunAsync(CoachSuggestion suggestion, Func<Task> action, DateTimeOffset resolvedAt, CancellationToken cancellationToken);
}
