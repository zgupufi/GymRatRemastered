using GymRatService.Common.DTOs.Coach;
using GymRatService.Common.Filtering;

namespace GymRatService.Service.Interfaces;

public interface ICoachService
{
    Task<PagedResult<CoachSuggestionDto>> GetPendingSuggestionsAsync(Guid userId, CoachSuggestionFilter filter, CancellationToken cancellationToken);

    Task<CoachWorkoutStateDto> GetWorkoutStateAsync(Guid userId, Guid workoutId, CancellationToken cancellationToken);

    Task<CoachSuggestionDto> ProposeExerciseChangeAsync(Guid userId, ProposeExerciseChangeRequest request, IReadOnlyList<string> userMessages, CancellationToken cancellationToken);

    Task<CoachSuggestionDto> ProposeExerciseSwapAsync(Guid userId, ProposeExerciseSwapRequest request, IReadOnlyList<string> userMessages, CancellationToken cancellationToken);

    Task<CoachSuggestionDto> ProposeDeloadAsync(Guid userId, ProposeDeloadRequest request, CancellationToken cancellationToken);

    Task<CoachSuggestionDto> ProposeWorkoutReplacementAsync(Guid userId, ProposeWorkoutReplacementRequest request, IReadOnlyList<string> userMessages, CancellationToken cancellationToken);

    Task<CoachSuggestionDto> ProposeWorkoutDeletionAsync(Guid userId, ProposeWorkoutDeletionRequest request, IReadOnlyList<string> userMessages, CancellationToken cancellationToken);

    Task ApplySuggestionAsync(Guid userId, Guid id, CancellationToken cancellationToken);

    Task DismissSuggestionAsync(Guid userId, Guid id, CancellationToken cancellationToken);
}
